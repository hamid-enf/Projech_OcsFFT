using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerBarrierPath
    {
        public string From { get; }
        public string To { get; }
        public double Volts { get; }
        public double LeakageAmps { get; }
        public double Heat => Volts*LeakageAmps;
        internal OpticalCouplerBarrierPath(string from,string to,double volts,double ohms)
        {
            From=from;
            To=to;
            Volts=volts;
            LeakageAmps=volts/ohms;
        }
    }
    public sealed class OpticalCouplerInterval
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public double InputVolts { get; }
        public double OutputVolts { get; }
        public double JunctionVolts { get; }
        public double LedCurrent { get; }
        public double OutputCurrent { get; }
        public double OutputSiemens { get; }
        public double LedKelvin { get; }
        public double DetectorKelvin { get; }
        public double Ambient { get; }
        public double OpticalEnergy { get; }
        public double OpticalIncrement { get; }
        public double Emitted { get; }
        public double Absorbed { get; }
        public double Escaped { get; }
        public double LedHeat { get; }
        public double OutputHeat { get; }
        public double BarrierHeat { get; }
        public double InterdieWatts { get; }
        public double LedThermalIncrement { get; }
        public double DetectorThermalIncrement { get; }
        public double ThermalIncrement => LedThermalIncrement+DetectorThermalIncrement;
        public double LedAmbientWork { get; }
        public double DetectorAmbientWork { get; }
        public double AmbientWork => LedAmbientWork+DetectorAmbientWork;
        public double FieldEnergy { get; }
        public double FieldIncrement { get; }
        public double FieldDefect { get; }
        public double TerminalWork { get; }
        public double CurrentLawResidual { get; }
        public double OpticalClosure => OpticalIncrement-Step*(Emitted-Absorbed-Escaped);
        public double LedThermalClosure => LedThermalIncrement+LedAmbientWork+Step*InterdieWatts-Step*(LedHeat+.5*BarrierHeat);
        public double DetectorThermalClosure => DetectorThermalIncrement+DetectorAmbientWork-Step*InterdieWatts-Step*(OutputHeat+Absorbed+.5*BarrierHeat);
        public double ElectricalClosure => TerminalWork-FieldIncrement-FieldDefect-Step*(InputVolts*LedCurrent+OutputHeat+BarrierHeat);
        public double CombinedClosure => TerminalWork-FieldIncrement-FieldDefect-OpticalIncrement-ThermalIncrement-AmbientWork-Step*Escaped;
        public double MaximumPinResidual { get; }
        public double MaximumObservationResidual { get; }
        public double CurrentSum { get; }
        public IReadOnlyDictionary<string,double> ReconstructedCurrents { get; }
        public IReadOnlyList<OpticalCouplerBarrierPath> BarrierPaths { get; }
        public OpticalCouplerInterval(PhysicalAssemblyRun run,string component,int index)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted optical interval required; initial assumptions are not current/power receipts.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.OpticalCoupler??throw new ArgumentException("Independent actual optical coupler required.");
            var point=run.Samples[index];
            var previous=run.Samples[index-1];
            Component=component;
            Start=previous.Seconds;
            End=point.Seconds;
            double V(string pin) => point.NodeVolts[part.Node(pin)];
            double Old(string pin) => previous.NodeVolts[part.Node(pin)];
            InputVolts=V("A")-V("K");
            OutputVolts=V("C")-V("E");
            LedCurrent=point.State(run.Layout,part,OpticalCouplerModel.Current);
            LedKelvin=point.State(run.Layout,part,OpticalCouplerModel.LedKelvin);
            DetectorKelvin=point.State(run.Layout,part,OpticalCouplerModel.DetectorKelvin);
            OpticalEnergy=point.State(run.Layout,part,OpticalCouplerModel.PhotonEnergy);
            OpticalIncrement=OpticalEnergy-previous.State(run.Layout,part,OpticalCouplerModel.PhotonEnergy);
            JunctionVolts=InputVolts-m.V("ledSeriesOhms")*LedCurrent;
            CurrentLawResidual=LedCurrent-m.JunctionCurrent(JunctionVolts,LedKelvin);
            Emitted=m.EmittedWatts(JunctionVolts,LedKelvin);
            Absorbed=m.AbsorbedWatts(OpticalEnergy);
            Escaped=m.EscapedWatts(OpticalEnergy);
            OutputSiemens=m.OutputSiemens(OpticalEnergy,DetectorKelvin);
            OutputCurrent=OutputSiemens*OutputVolts;
            LedHeat=InputVolts*LedCurrent-Emitted;
            OutputHeat=OutputCurrent*OutputVolts;
            Ambient=part.Environment.At((Start+End)*.5);
            InterdieWatts=m.V("interdieConductance")*(LedKelvin-DetectorKelvin);
            LedThermalIncrement=m.V("ledThermalCapacity")*(LedKelvin-previous.State(run.Layout,part,OpticalCouplerModel.LedKelvin));
            DetectorThermalIncrement=m.V("detectorThermalCapacity")*(DetectorKelvin-previous.State(run.Layout,part,OpticalCouplerModel.DetectorKelvin));
            LedAmbientWork=Step*m.V("ledAmbientConductance")*(LedKelvin-Ambient);
            DetectorAmbientWork=Step*m.V("detectorAmbientConductance")*(DetectorKelvin-Ambient);
            var currents=OpticalCouplerModel.Pins.ToDictionary(p=>p,p=>0.0,StringComparer.Ordinal);
            double stored=0,oldStored=0,defect=0,capacitorWork=0,barrier=0,observation=0;
            void Pair(string from,string to,double amps)
            {
                currents[from]+=amps;
                currents[to]-=amps;
            }
            void Compare(string key,double expected)
            {
                if(!point.Observations.TryGetValue(component+".optical-coupler."+key,out var actual)) throw new ArgumentException("Missing actual optical receipt: "+key);
                observation=Math.Max(observation,Math.Abs(actual.Value-expected));
            }
            Pair("A","K",LedCurrent);
            Pair("C","E",OutputCurrent);
            var barriers=new List<OpticalCouplerBarrierPath>();
            foreach(string left in new[] {"A","K"})
                foreach(string right in new[] {"C","E"})
                {
                    var path=new OpticalCouplerBarrierPath(left,right,V(left)-V(right),m.V("isolationOhms"));
                    barriers.Add(path);
                    Pair(left,right,path.LeakageAmps);
                    barrier+=path.Heat;
                    Compare("barrier."+left+right+".volts",path.Volts);
                    Compare("barrier."+left+right+".amps",path.LeakageAmps);
                }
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
            Capacitor("led","A","K",m.V("ledFarads"));
            Capacitor("detector","C","E",m.V("outputFarads"));
            foreach(string left in new[] {"A","K"})
                foreach(string right in new[] {"C","E"}) Capacitor("barrier."+left+right,left,right,m.V("isolationFarads"));
            BarrierHeat=barrier;
            FieldEnergy=stored;
            FieldIncrement=stored-oldStored;
            FieldDefect=defect;
            TerminalWork=Step*OpticalCouplerModel.Pins.Sum(pin=>V(pin)*point.TerminalCurrents[component+":"+pin]);
            MaximumPinResidual=OpticalCouplerModel.Pins.Max(pin=>Math.Abs(currents[pin]-point.TerminalCurrents[component+":"+pin]));
            CurrentSum=currents.Values.Sum();
            Compare("input-volts",InputVolts);
            Compare("junction-volts",JunctionVolts);
            Compare("led-current",LedCurrent);
            Compare("semiconductor-current",m.SemiconductorCurrent(JunctionVolts,LedKelvin));
            Compare("output-volts",OutputVolts);
            Compare("output-current",OutputCurrent);
            Compare("output-siemens",OutputSiemens);
            Compare("photo-siemens",m.PhotoSiemens(Absorbed));
            Compare("led-kelvin",LedKelvin);
            Compare("detector-kelvin",DetectorKelvin);
            Compare("ambient",Ambient);
            Compare("optical-energy",OpticalEnergy);
            Compare("optical-increment",OpticalIncrement);
            Compare("emitted",Emitted);
            Compare("absorbed",Absorbed);
            Compare("escaped",Escaped);
            Compare("led-heat",LedHeat);
            Compare("output-heat",OutputHeat);
            Compare("barrier-heat",BarrierHeat);
            Compare("interdie",InterdieWatts);
            Compare("led-thermal-increment",LedThermalIncrement);
            Compare("detector-thermal-increment",DetectorThermalIncrement);
            Compare("led-ambient-work",LedAmbientWork);
            Compare("detector-ambient-work",DetectorAmbientWork);
            Compare("field-energy",FieldEnergy);
            Compare("field-increment",FieldIncrement);
            Compare("field-defect",FieldDefect);
            Compare("capacitor-work",capacitorWork);
            MaximumObservationResidual=observation;
            ReconstructedCurrents=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(currents);
            BarrierPaths=barriers.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" independently reconstructed optical interval\n");
            text.AppendLine("Actual ["+N(Start)+", "+N(End)+"] s | LED terminal/junction "+N(InputVolts)+" / "+N(JunctionVolts)+" V | conduction "+N(LedCurrent)+" A");
            text.AppendLine("Actual detector "+N(OutputVolts)+" V / "+N(OutputCurrent)+" A / "+N(OutputSiemens)+" S | independent LED/detector "+N(LedKelvin)+" / "+N(DetectorKelvin)+" K");
            text.AppendLine("Optical inventory "+N(OpticalEnergy)+" J; increment "+N(OpticalIncrement)+" J; emitted/absorbed/escaped "+N(Emitted)+" / "+N(Absorbed)+" / "+N(Escaped)+" W");
            text.AppendLine("All-four-pin work "+N(TerminalWork)+" J; field increment/BE defect "+N(FieldIncrement)+" / "+N(FieldDefect)+" J");
            text.AppendLine("LED/output/barrier heat "+N(LedHeat)+" / "+N(OutputHeat)+" / "+N(BarrierHeat)+" W; interdie signed LED-to-detector "+N(InterdieWatts)+" W");
            text.AppendLine("Thermal increment "+N(ThermalIncrement)+" J; signed chamber export "+N(AmbientWork)+" J; escaped optical export "+N(Step*Escaped)+" J");
            text.AppendLine("Electrical/optical/LED-thermal/detector-thermal/combined closure "+N(ElectricalClosure)+" / "+N(OpticalClosure)+" / "+N(LedThermalClosure)+" / "+N(DetectorThermalClosure)+" / "+N(CombinedClosure)+" J");
            text.AppendLine("Current-law residual "+N(CurrentLawResidual)+" A; pin reconstruction maximum "+N(MaximumPinResidual)+" A; reconstructed pin sum "+N(CurrentSum)+" A; mixed-unit observation residual "+N(MaximumObservationResidual));
            text.AppendLine("Output electrical energy is delivered by the actual detector circuit, not by an invented optical current gain. Absorbed light enters detector heat; escaped light leaves the modeled enclosure. Initial optical inventory and numerical BE field defect are not physical heat or source work. Cross-barrier leakage/displacement prevents claiming ideal isolation.");
            return text.ToString();
        }
    }
}
