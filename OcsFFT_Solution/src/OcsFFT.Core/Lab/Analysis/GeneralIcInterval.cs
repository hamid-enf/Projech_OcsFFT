using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class GeneralIcBranchReceipt
    {
        public string Name { get; }
        public string From { get; }
        public string To { get; }
        public double Voltage { get; }
        public double Amps { get; }
        public double Ohms { get; }
        public double Watts => Voltage*Amps;
        internal GeneralIcBranchReceipt(string name,string from,string to,double voltage,double ohms)
        {
            Name=name;
            From=from;
            To=to;
            Voltage=voltage;
            Ohms=ohms;
            Amps=voltage/ohms;
        }
    }
    public sealed class GeneralIcInterval
    {
        public string Component { get; }
        public GeneralIcFunction Function { get; }
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public bool IntervalEnabled { get; }
        public int DrivenWord { get; }
        public int CommittedWord { get; }
        public int CommittedLatch { get; }
        public int CommittedShift { get; }
        public bool CommittedPending { get; }
        public double? CommittedDue { get; }
        public bool CommittedPowered { get; }
        public bool CommittedShutdown { get; }
        public double Supply { get; }
        public double Kelvin { get; }
        public double Ambient { get; }
        public double IdleAmps { get; }
        public double HeatWatts { get; }
        public double PinCapacitorIncrement { get; }
        public double PinCapacitorDefect { get; }
        public double PinCapacitorWork { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double ActualTerminalWork { get; }
        public double MaximumPinReconstructionResidual { get; }
        public int GrayInputs { get; }
        public double ElectricalClosure => ActualTerminalWork-Step*HeatWatts-PinCapacitorIncrement-PinCapacitorDefect;
        public double CombinedClosure => ActualTerminalWork-ThermalIncrement-AmbientWork-PinCapacitorIncrement-PinCapacitorDefect;
        public IReadOnlyList<GeneralIcBranchReceipt> Branches { get; }
        public IReadOnlyDictionary<string,double> ActualPinCurrents { get; }
        public IReadOnlyDictionary<string,double> DisplacementCurrents { get; }
        public IReadOnlyDictionary<string,double> PinVoltages { get; }
        public GeneralIcInterval(PhysicalAssemblyRun run,string component,int index)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Existing actual accepted general IC interval required; initialization carries no current/work evidence.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.GeneralIc??throw new ArgumentException("Actual retained finite-pin general IC construction required.");
            var sample=run.Samples[index];
            var previous=run.Samples[index-1];
            if(!sample.HasIntervalReceipt||sample.Seconds<=previous.Seconds) throw new ArgumentException("Increasing accepted endpoints required.");
            double O(string key,string unit)
            {
                if(!sample.Observations.TryGetValue(part.Id+".general-ic."+key,out var value)||value.Unit!=unit) throw new ArgumentException("Missing dimensioned actual general IC evidence: "+key);
                return value.Value;
            }
            double V(string pin) => sample.NodeVolts[part.Node(pin)]-sample.NodeVolts[part.Node("VSS")];
            Component=component;
            Function=m.Function;
            Start=previous.Seconds;
            End=sample.Seconds;
            Supply=V("VDD");
            Kelvin=sample.State(run.Layout,part,GeneralIcModel.Junction);
            Ambient=part.Environment.At(Start+Step*.5);
            IntervalEnabled=O("interval-enabled","1")!=0;
            DrivenWord=(int)O("interval-driven-word","1");
            GrayInputs=(int)O("input-gray-count","1");
            var pins=part.PinIds.ToDictionary(p=>p,p=>0.0,StringComparer.Ordinal);
            var branches=new List<GeneralIcBranchReceipt>();
            void Branch(string a,string b,double ohms,string name)
            {
                var branch=new GeneralIcBranchReceipt(name,a,b,V(a)-V(b),ohms);
                branches.Add(branch);
                pins[a]+=branch.Amps;
                pins[b]-=branch.Amps;
            }
            foreach(string pin in m.DigitalInputs.Concat(m.AnalogPins))
                if(pin!="DISCH"&&pin!="CTRL") Branch(pin,"VSS",m.V("inputOhms"),"input."+pin);
            foreach(string pin in m.OutputPins)
            {
                bool high=GeneralIcHybrid.OutputHigh(m,pin,DrivenWord);
                bool active=IntervalEnabled&&GeneralIcHybrid.OutputEnabled(m,pin,DrivenWord);
                if(m.Function==GeneralIcFunction.OpenDrainComparator) Branch(pin,"VSS",active&&!high?m.V("outputLowOhms"):m.V("offOhms"),"output."+pin+".sink");
                else
                {
                    Branch("VDD",pin,active&&high?m.V("outputHighOhms"):m.V("offOhms"),"output."+pin+".source");
                    Branch(pin,"VSS",active&&!high?m.V("outputLowOhms"):m.V("offOhms"),"output."+pin+".sink");
                }
            }
            if(m.Function==GeneralIcFunction.TimerLatch)
            {
                Branch("VDD","CTRL",m.V("controlTopOhms"),"timer.control-top");
                Branch("CTRL","VSS",m.V("controlBottomOhms"),"timer.control-bottom");
                Branch("DISCH","VSS",IntervalEnabled&&(DrivenWord&1)==0?m.V("dischargeOhms"):m.V("offOhms"),"timer.discharge");
            }
            if(m.IsAnalog)
            {
                double ohms=m.SwitchResistance(Kelvin);
                if(m.Function==GeneralIcFunction.BilateralSwitch) Branch("A","B",IntervalEnabled&&(DrivenWord&1)!=0?ohms:m.V("offOhms"),"channel.A-B");
                else
                    for(int channel=0;channel<4;channel++) Branch("COM","X"+channel,IntervalEnabled&&(DrivenWord&4)!=0&&(DrivenWord&3)==channel?ohms:m.V("offOhms"),"channel.COM-X"+channel);
            }
            PeripheralIcOutputs.DacBranches(m,DrivenWord,IntervalEnabled,Branch);
            PowerTransferBranches.Reconstruct(m,DrivenWord,IntervalEnabled,Kelvin,V,Branch);
            IdleAmps=IntervalEnabled?m.V("idleAmps"):0;
            pins["VDD"]+=IdleAmps;
            pins["VSS"]-=IdleAmps;
            HeatWatts=branches.Sum(b=>b.Watts)+Supply*IdleAmps;
            double stored=0,beforeStored=0,defect=0,capacitorWork=0;
            var displacement=part.PinIds.ToDictionary(p=>p,p=>0.0,StringComparer.Ordinal);
            foreach(string pin in m.Pins.Where(p=>p!="VDD"&&p!="VSS"))
            {
                double v=V(pin),old=previous.NodeVolts[part.Node(pin)]-previous.NodeVolts[part.Node("VSS")],c=m.V("pinCapacitance");
                double current=c*(v-old)/Step;
                displacement[pin]+=current;
                displacement["VSS"]-=current;
                pins[pin]+=current;
                pins["VSS"]-=current;
                stored+=.5*c*v*v;
                beforeStored+=.5*c*old*old;
                defect+=.5*c*(v-old)*(v-old);
                capacitorWork+=Step*v*current;
            }
            PinCapacitorIncrement=stored-beforeStored;
            PinCapacitorDefect=defect;
            PinCapacitorWork=capacitorWork;
            ThermalIncrement=m.V("thermalCapacity")*(Kelvin-previous.State(run.Layout,part,GeneralIcModel.Junction));
            AmbientWork=Step*m.V("ambientConductance")*(Kelvin-Ambient);
            ActualTerminalWork=Step*part.PinIds.Sum(pin=>sample.NodeVolts[part.Node(pin)]*sample.TerminalCurrents[part.Id+":"+pin]);
            var actual=part.PinIds.ToDictionary(pin=>pin,pin=>sample.TerminalCurrents[part.Id+":"+pin],StringComparer.Ordinal);
            MaximumPinReconstructionResidual=part.PinIds.Max(pin=>Math.Abs(pins[pin]-actual[pin]));
            Branches=branches.AsReadOnly();
            ActualPinCurrents=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(actual);
            DisplacementCurrents=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(displacement);
            PinVoltages=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(part.PinIds.ToDictionary(pin=>pin,V,StringComparer.Ordinal));
            double Memory(string key) => sample.NextMemory.Get(GeneralIcHybrid.Key(part.Id,key));
            CommittedWord=(int)Memory("driven");
            CommittedLatch=(int)Memory("latch");
            CommittedShift=(int)Memory("shift");
            CommittedPending=Memory("pending")!=0;
            CommittedDue=CommittedPending?Memory("due"):null;
            CommittedPowered=Memory("powered")!=0;
            CommittedShutdown=Memory("shutdown")!=0;
            if(Math.Abs(HeatWatts-O("heat","W"))>1e-10+1e-9*Math.Abs(HeatWatts)) throw new ArgumentException("Independently reconstructed actual IC branch heat differs from accepted stamp evidence.");
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual finite-pin general IC accepted interval / "+Component+" / "+Function+"\n");
            text.AppendLine("("+N(Start)+", "+N(End)+"] s; supply = "+N(Supply)+" V; interval enabled = "+IntervalEnabled+"; actual interval driven word = "+DrivenWord);
            text.AppendLine("Next committed output / latch / shift words = "+CommittedWord+" / "+CommittedLatch+" / "+CommittedShift+"; pending = "+CommittedPending+"; due = "+(CommittedDue.HasValue?N(CommittedDue.Value)+" s":"none"));
            text.AppendLine("Next committed powered / thermal shutdown = "+CommittedPowered+" / "+CommittedShutdown+"; gray-band inputs at this endpoint = "+GrayInputs);
            foreach(string pin in ActualPinCurrents.Keys) text.AppendLine(pin+": actual V relative to VSS = "+N(PinVoltages[pin])+" V; into-device current = "+N(ActualPinCurrents[pin])+" A; displacement component = "+N(DisplacementCurrents[pin])+" A");
            text.AppendLine("Actual branch/idle heat = "+N(HeatWatts)+" W; junction / ambient = "+N(Kelvin)+" / "+N(Ambient)+" K");
            text.AppendLine("Actual terminal work / pin-C increment / pin-C BE defect = "+N(ActualTerminalWork)+" / "+N(PinCapacitorIncrement)+" / "+N(PinCapacitorDefect)+" J");
            text.AppendLine("Thermal increment / signed ambient export = "+N(ThermalIncrement)+" / "+N(AmbientWork)+" J");
            text.AppendLine("Electrical / combined closures = "+N(ElectricalClosure)+" / "+N(CombinedClosure)+" J; maximum pin reconstruction residual = "+N(MaximumPinReconstructionResidual)+" A");
            text.AppendLine("The preceding interval uses its own driven word. A newly committed delayed event changes the next interval, not the current receipt. Digital/control memory is not an invented electrical energy reservoir. Branch heat transfers into solved junction storage; numerical pin-capacitor defects are not physical heaters.");
            text.AppendLine("Accepted endpoint sampling cannot establish hidden crossings, analog metastability, continuous-time setup/hold margins or a calibrated propagation/bounce/noise waveform. These are explicit educational macros, not commercial PN/pinout/timing certification.");
            return text.ToString();
        }
    }
}
