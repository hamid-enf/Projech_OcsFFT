using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldConstitutive
    {
        public IReadOnlyDictionary<string,double> Currents { get; }
        public IReadOnlyDictionary<string,AssemblyQuantity> Observations { get; }
        public int Command { get; }
        public double GateVolts { get; }
        public double AbsorptionVolts { get; }
        public double Kelvin { get; }
        public double Ambient { get; }
        public double GateResidual { get; }
        public double AbsorptionResidual { get; }
        public double ResidualWork { get; }
        public double ChannelSiemens { get; }
        public double Heat { get; }
        public double FieldEnergy { get; }
        public double FieldIncrement { get; }
        public double FieldDefect { get; }
        public double CapacitorWork { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double ThermalResidual => ThermalIncrement+AmbientWork-Step*Heat;
        public double Step { get; }
        public TrackHoldConstitutive(TrackHoldModel m,int command,double step,Func<string,double> relative,Func<string,double> previous,
            double gate,double oldGate,double absorption,double oldAbsorption,double kelvin,double oldKelvin,double ambient)
        {
            if(m==null||relative==null||previous==null||command< -1||command>1||!double.IsFinite(step)||step<=0) throw new ArgumentException("Complete actual track/hold interval required.");
            Command=command;
            Step=step;
            GateVolts=gate;
            AbsorptionVolts=absorption;
            Kelvin=kelvin;
            Ambient=ambient;
            var currents=TrackHoldModel.Pins.ToDictionary(p=>p,p=>0.0,StringComparer.Ordinal);
            var observations=new Dictionary<string,AssemblyQuantity>(StringComparer.Ordinal);
            double heat=0,energy=0,oldEnergy=0,defect=0,capWork=0;
            void O(string key,string unit,double value) => observations.Add(key,new AssemblyQuantity(unit,value));
            void Pair(string from,string to,double amps)
            {
                currents[from]+=amps;
                currents[to]-=amps;
            }
            void Resistance(string name,string from,string to,double ohms)
            {
                double voltage=relative(from)-relative(to),amps=voltage/ohms;
                Pair(from,to,amps);
                heat+=voltage*amps;
                O(name+".volts","V",voltage);
                O(name+".amps","A",amps);
                O(name+".ohms","ohm",ohms);
                O(name+".heat","W",voltage*amps);
            }
            double Cap(string name,double voltage,double old,double farads)
            {
                double amps=farads*(voltage-old)/step;
                energy+=.5*farads*voltage*voltage;
                oldEnergy+=.5*farads*old*old;
                defect+=.5*farads*(voltage-old)*(voltage-old);
                capWork+=step*voltage*amps;
                O(name+".volts","V",voltage);
                O(name+".charge","C",farads*voltage);
                O(name+".amps","A",amps);
                O(name+".field","J",.5*farads*voltage*voltage);
                return amps;
            }
            double supply=relative("VDD");
            double high=(supply-gate)/m.V(command==1?"gateOnOhms":"gateOffOhms");
            double low=gate/m.V(command==1?"gateOffOhms":"gateOnOhms");
            double highHeat=(supply-gate)*high,lowHeat=gate*low;
            heat+=highHeat+lowHeat;
            Pair("VDD","VSS",high);
            double baseAmps=Cap("gate.base",gate,oldGate,m.V("gateFarads"));
            double holdAmps=Cap("gate.hold",gate-relative("H"),oldGate-previous("H"),m.V("feedthroughFarads"));
            double inputAmps=Cap("gate.input",gate-relative("IN"),oldGate-previous("IN"),m.V("feedthroughFarads"));
            Pair("H","VSS",-holdAmps);
            Pair("IN","VSS",-inputAmps);
            GateResidual=baseAmps+holdAmps+inputAmps-high+low;
            ChannelSiemens=m.Siemens(gate,kelvin);
            Resistance("sample","IN","H",1/ChannelSiemens);
            Pair("H","VSS",Cap("hold",relative("H"),previous("H"),m.V("holdFarads")));
            double absorptionCurrent=(relative("H")-absorption)/m.V("absorptionOhms");
            Pair("H","VSS",absorptionCurrent);
            double absorptionHeat=(relative("H")-absorption)*absorptionCurrent;
            heat+=absorptionHeat;
            double absorptionCap=Cap("absorption",absorption,oldAbsorption,m.V("absorptionFarads"));
            AbsorptionResidual=absorptionCap-absorptionCurrent;
            ResidualWork=step*(gate*GateResidual+absorption*AbsorptionResidual);
            // Both buffer rail paths are real resistors. The hold node is sensed without ideal output forcing.
            double fraction=supply>0?Math.Clamp(relative("H")/supply,0,1):0;
            double scale=command>=0?1/m.V("outputOhms"):0;
            double sourceG=1/m.V("outputOffOhms")+scale*fraction;
            double sinkG=1/m.V("outputOffOhms")+scale*(1-fraction);
            Resistance("buffer.source","VDD","OUT",1/sourceG);
            Resistance("buffer.sink","OUT","VSS",1/sinkG);
            foreach(string pin in TrackHoldModel.Pins.Where(p=>p!="VDD"&&p!="VSS"))
            {
                Pair(pin,"VSS",Cap("pin."+pin,relative(pin),previous(pin),m.V("pinFarads")));
                Resistance("leak."+pin,pin,"VSS",m.V(pin=="TRACK"?"logicLeakOhms":"signalLeakOhms"));
            }
            Resistance("supply-leak","VDD","VSS",m.V("supplyLeakOhms"));
            double bias=command>=0?m.V("biasAmps"):0;
            Pair("VDD","VSS",bias);
            heat+=supply*bias;
            Heat=heat;
            FieldEnergy=energy;
            FieldIncrement=energy-oldEnergy;
            FieldDefect=defect;
            CapacitorWork=capWork;
            ThermalIncrement=m.V("thermalCapacity")*(kelvin-oldKelvin);
            AmbientWork=step*m.V("ambientConductance")*(kelvin-ambient);
            O("command","1",command);
            O("gate","V",gate);
            O("gate.high-amps","A",high);
            O("gate.low-amps","A",low);
            O("gate.high-heat","W",highHeat);
            O("gate.low-heat","W",lowHeat);
            O("gate.residual","A",GateResidual);
            O("sample.siemens","S",ChannelSiemens);
            O("absorption.resistor-amps","A",absorptionCurrent);
            O("absorption.heat","W",absorptionHeat);
            O("absorption.residual","A",AbsorptionResidual);
            O("buffer.fraction","1",fraction);
            O("bias","A",bias);
            O("kelvin","K",kelvin);
            O("ambient","K",ambient);
            O("heat","W",Heat);
            O("field-energy","J",FieldEnergy);
            O("field-increment","J",FieldIncrement);
            O("field-defect","J",FieldDefect);
            O("capacitor-work","J",CapacitorWork);
            O("thermal-increment","J",ThermalIncrement);
            O("ambient-work","J",AmbientWork);
            O("thermal-residual","J",ThermalResidual);
            O("internal-residual-work","J",ResidualWork);
            Currents=new ReadOnlyDictionary<string,double>(currents);
            Observations=new ReadOnlyDictionary<string,AssemblyQuantity>(observations);
        }
    }
}
