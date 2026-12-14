using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyChargePumpStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add,Func<string,double> initialPin)
        {
            var model=part.Analog?.ChargePump;
            if(model==null) return;
            model.RequirePins(pin=>initialPin(pin)-initialPin("VSS"));
            model.RequireKelvin(part.Environment.Before);
            model.RequireKelvin(part.Environment.During);
            if(part.Environment.Timeline!=null)
                foreach(var edge in part.Environment.Timeline.Edges) model.RequireKelvin(edge.ValueAfter);
            add(ChargePumpModel.Temperature,"K",model.V("initialKelvin"),model.V("minimumKelvin"),model.V("maximumKelvin"),300,1e-8);
        }
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval interval)
        {
            var model=part.Analog.ChargePump;
            double kelvin=e.State(part,ChargePumpModel.Temperature),oldKelvin=layout.State(interval.Previous,part,ChargePumpModel.Temperature);
            var phase=ChargePumpHybrid.Phase(model,part.Id,interval.Memory,interval.Midpoint);
            double heat=0,stored=0,previousStored=0,capacitorWork=0,defect=0;
            void O(string key,string unit,double value) => e.Observe(part,"charge-pump."+key,unit,value);
            void Resistor(string from,string to,double ohms,string name)
            {
                double volts=e.Voltage(part,from,to),amps=volts/ohms;
                e.Pair(part,from,to,amps);
                heat+=volts*amps;
                O(name+".volts","V",volts);
                O(name+".amps","A",amps);
                O(name+".ohms","ohm",ohms);
                O(name+".heat","W",volts*amps);
            }
            foreach(var path in model.Paths)
            {
                Resistor(path.From,path.To,model.Resistance(path,phase,kelvin),path.Id);
                O(path.Id+".active","1",model.Active(path,phase)?1:0);
            }
            Resistor("EN","VSS",model.V("enableOhms"),"enable-leakage");
            Resistor("OUT","VSS",model.V("outputBleedOhms"),"output-leakage");
            Resistor("VDD","VSS",model.V("offSupplyOhms"),"supply-leakage");
            double supply=e.Voltage(part,"VDD","VSS");
            double bias=ChargePumpHybrid.Enabled(interval.Memory,part.Id)&&!ChargePumpHybrid.Shutdown(interval.Memory,part.Id)?model.V("idleAmps"):0;
            e.Pair(part,"VDD","VSS",bias);
            heat+=supply*bias;
            foreach(string pin in ChargePumpModel.Pins.Where(p=>p!="VDD"&&p!="VSS"))
            {
                double volts=e.Voltage(part,pin,"VSS");
                double old=layout.Pin(interval.Previous,part,pin)-layout.Pin(interval.Previous,part,"VSS");
                double c=model.V("pinFarads"),amps=c*(volts-old)/interval.Step;
                e.Pair(part,pin,"VSS",amps);
                stored+=.5*c*volts*volts;
                previousStored+=.5*c*old*old;
                capacitorWork+=interval.Step*volts*amps;
                defect+=.5*c*(volts-old)*(volts-old);
                O("pin."+pin+".charge","C",c*volts);
                O("pin."+pin+".displacement","A",amps);
            }
            double ambient=part.Environment.At(interval.Midpoint);
            double thermal=model.V("thermalCapacity")*(kelvin-oldKelvin);
            double ambientWork=interval.Step*model.V("ambientConductance")*(kelvin-ambient);
            e.Equation(part,ChargePumpModel.Temperature,thermal+ambientWork-interval.Step*heat);
            O("phase","1",(int)phase);
            O("enabled","1",ChargePumpHybrid.Enabled(interval.Memory,part.Id)?1:0);
            O("shutdown","1",ChargePumpHybrid.Shutdown(interval.Memory,part.Id)?1:0);
            O("origin","s",ChargePumpHybrid.Origin(interval.Memory,part.Id));
            O("temperature","K",kelvin);
            O("ambient","K",ambient);
            O("bias-current","A",bias);
            O("heat","W",heat);
            O("stored-pin-energy","J",stored);
            O("pin-energy-increment","J",stored-previousStored);
            O("pin-method-defect","J",defect);
            O("pin-capacitor-work","J",capacitorWork);
            O("thermal-increment","J",thermal);
            O("ambient-work","J",ambientWork);
            O("thermal-closure","J",thermal+ambientWork-interval.Step*heat);
            if(e.Strict)
            {
                model.RequirePins(pin=>e.Voltage(part,pin,"VSS"));
                model.RequireKelvin(kelvin);
                model.RequireKelvin(ambient);
                foreach(string pin in ChargePumpModel.Pins)
                    if(Math.Abs(e.Currents[part.Id+":"+pin])>model.V("maximumPinAmps")) throw new InvalidOperationException("Actual pump terminal conduction/displacement current exceeds support; no hidden clamp is introduced.");
                if(interval.Step>model.V("maximumStep")*(1+1e-10)) throw new InvalidOperationException("Accepted pump interval exceeds explicit independent model step support.");
            }
        }
    }
}
