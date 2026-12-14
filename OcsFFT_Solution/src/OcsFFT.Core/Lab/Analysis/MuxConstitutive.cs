using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MuxConstitutive
    {
        public IReadOnlyDictionary<string,double> Currents { get; }
        public IReadOnlyDictionary<string,AssemblyQuantity> Observations { get; }
        public IReadOnlyList<double> GateResiduals { get; }
        public IReadOnlyList<double> GateVolts { get; }
        public IReadOnlyList<double> ChannelSiemens { get; }
        public int Selected { get; }
        public double Step { get; }
        public double Kelvin { get; }
        public double Ambient { get; }
        public double Heat { get; }
        public double FieldEnergy { get; }
        public double FieldIncrement { get; }
        public double FieldDefect { get; }
        public double CapacitorWork { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double ThermalResidual => ThermalIncrement+AmbientWork-Step*Heat;
        public double GateResidualWork { get; }
        public MuxConstitutive(AnalogMultiplexerModel m,int selected,double step,Func<string,double> relative,Func<string,double> previous,
            IReadOnlyList<double> gates,IReadOnlyList<double> oldGates,double kelvin,double oldKelvin,double ambient)
        {
            if(m==null||relative==null||previous==null||gates==null||oldGates==null) throw new ArgumentNullException();
            if(selected< -1||selected>3||gates.Count!=4||oldGates.Count!=4||!double.IsFinite(step)||step<=0) throw new ArgumentException("Complete four-gate actual multiplexer interval required.");
            Selected=selected;
            Step=step;
            Kelvin=kelvin;
            Ambient=ambient;
            var currents=AnalogMultiplexerModel.Pins.ToDictionary(p=>p,p=>0.0,StringComparer.Ordinal);
            var observations=new Dictionary<string,AssemblyQuantity>(StringComparer.Ordinal);
            var residuals=new double[4];
            var conductances=new double[4];
            double heat=0,energy=0,oldEnergy=0,defect=0,capWork=0,residualWork=0;
            void O(string key,string unit,double value) => observations.Add(key,new AssemblyQuantity(unit,value));
            void Pair(string a,string b,double amps)
            {
                currents[a]+=amps;
                currents[b]-=amps;
            }
            void Resistor(string name,string a,string b,double siemens)
            {
                double volts=relative(a)-relative(b),amps=volts*siemens;
                Pair(a,b,amps);
                heat+=volts*amps;
                O(name+".volts","V",volts);
                O(name+".amps","A",amps);
                O(name+".siemens","S",siemens);
                O(name+".heat","W",volts*amps);
            }
            double Capacitor(string name,double volts,double old,double farads)
            {
                double amps=farads*(volts-old)/step;
                energy+=.5*farads*volts*volts;
                oldEnergy+=.5*farads*old*old;
                defect+=.5*farads*(volts-old)*(volts-old);
                capWork+=step*volts*amps;
                O(name+".volts","V",volts);
                O(name+".charge","C",farads*volts);
                O(name+".amps","A",amps);
                return amps;
            }
            double supply=relative("VDD");
            for(int channel=0;channel<4;channel++)
            {
                string prefix="gate."+channel,signal="X"+channel;
                double gate=gates[channel],old=oldGates[channel];
                double high=(supply-gate)/(selected==channel?m.V("gateOnOhms"):m.V("gateOffOhms"));
                double low=gate/(selected==channel?m.V("gateOffOhms"):m.V("gateOnOhms"));
                double highHeat=(supply-gate)*high,lowHeat=gate*low;
                heat+=highHeat+lowHeat;
                Pair("VDD","VSS",high);
                double baseAmps=Capacitor(prefix+".base",gate,old,m.V("gateFarads"));
                double commonAmps=Capacitor(prefix+".common",gate-relative("COM"),old-previous("COM"),m.V("feedthroughFarads"));
                double signalAmps=Capacitor(prefix+".signal",gate-relative(signal),old-previous(signal),m.V("feedthroughFarads"));
                Pair("COM","VSS",-commonAmps);
                Pair(signal,"VSS",-signalAmps);
                residuals[channel]=baseAmps+commonAmps+signalAmps-high+low;
                residualWork+=step*gate*residuals[channel];
                conductances[channel]=m.Siemens(gate,kelvin);
                Resistor("channel."+channel,"COM",signal,conductances[channel]);
                O(prefix+".volts","V",gate);
                O(prefix+".command","1",selected==channel?1:0);
                O(prefix+".high-amps","A",high);
                O(prefix+".low-amps","A",low);
                O(prefix+".high-heat","W",highHeat);
                O(prefix+".low-heat","W",lowHeat);
                O(prefix+".residual","A",residuals[channel]);
                O(prefix+".weight","1",m.Weight(gate));
            }
            foreach(string pin in AnalogMultiplexerModel.Pins.Where(p=>p!="VDD"&&p!="VSS"))
            {
                Pair(pin,"VSS",Capacitor("pin."+pin,relative(pin),previous(pin),m.V("pinFarads")));
                bool logic=pin=="EN"||pin=="S0"||pin=="S1";
                Resistor("leak."+pin,pin,"VSS",1/m.V(logic?"logicLeakOhms":"signalLeakOhms"));
            }
            Resistor("supply-leak","VDD","VSS",1/m.V("supplyLeakOhms"));
            double bias=selected>=0?m.V("biasAmps"):0;
            Pair("VDD","VSS",bias);
            heat+=supply*bias;
            Heat=heat;
            FieldEnergy=energy;
            FieldIncrement=energy-oldEnergy;
            FieldDefect=defect;
            CapacitorWork=capWork;
            ThermalIncrement=m.V("thermalCapacity")*(kelvin-oldKelvin);
            AmbientWork=step*m.V("ambientConductance")*(kelvin-ambient);
            GateResidualWork=residualWork;
            O("selection","1",selected);
            O("kelvin","K",kelvin);
            O("ambient","K",ambient);
            O("heat","W",Heat);
            O("bias","A",bias);
            O("field-energy","J",FieldEnergy);
            O("field-increment","J",FieldIncrement);
            O("field-defect","J",FieldDefect);
            O("capacitor-work","J",CapacitorWork);
            O("thermal-increment","J",ThermalIncrement);
            O("ambient-work","J",AmbientWork);
            O("thermal-residual","J",ThermalResidual);
            O("gate-residual-work","J",GateResidualWork);
            Currents=new ReadOnlyDictionary<string,double>(currents);
            Observations=new ReadOnlyDictionary<string,AssemblyQuantity>(observations);
            GateResiduals=Array.AsReadOnly(residuals);
            GateVolts=Array.AsReadOnly(gates.ToArray());
            ChannelSiemens=Array.AsReadOnly(conductances);
        }
    }
}
