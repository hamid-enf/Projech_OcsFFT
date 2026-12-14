using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyDifferentialLinkStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add,Func<string,double> initialPin)
        {
            var model=part.Analog?.DifferentialLink;
            if(model==null) return;
            model.RequirePins(pin=>initialPin(pin)-initialPin("VSS"));
            model.RequireKelvin(part.Environment.Before);
            model.RequireKelvin(part.Environment.During);
            if(part.Environment.Timeline!=null)
                foreach(var edge in part.Environment.Timeline.Edges) model.RequireKelvin(edge.ValueAfter);
            add(DifferentialLinkModel.Drive,"1",model.V("initialDrive"),-1,1,1,1e-9);
            add(DifferentialLinkModel.Temperature,"K",model.V("initialKelvin"),model.V("minimumKelvin"),model.V("maximumKelvin"),300,1e-8);
        }
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval interval)
        {
            var model=part.Analog.DifferentialLink;
            double weight=e.State(part,DifferentialLinkModel.Drive),kelvin=e.State(part,DifferentialLinkModel.Temperature);
            double oldWeight=layout.State(interval.Previous,part,DifferentialLinkModel.Drive),oldKelvin=layout.State(interval.Previous,part,DifferentialLinkModel.Temperature);
            bool drive=DifferentialLinkHybrid.Bit(interval.Memory,part.Id,"driver-enabled");
            bool receive=DifferentialLinkHybrid.Bit(interval.Memory,part.Id,"receiver-enabled");
            bool receiver=DifferentialLinkHybrid.Bit(interval.Memory,part.Id,"receiver");
            bool live=DifferentialLinkHybrid.Bit(interval.Memory,part.Id,"powered")&&!DifferentialLinkHybrid.Bit(interval.Memory,part.Id,"shutdown");
            double u=Math.Clamp(weight,-1,1),gOn=drive?1/model.DriverResistance(kelvin):0,gOff=1/model.V("offOhms");
            double heat=0,stored=0,oldStored=0,defect=0,capacitorWork=0;
            void O(string key,string unit,double value) => e.Observe(part,"differential-link."+key,unit,value);
            void Branch(string name,string from,string to,double conductance)
            {
                double volts=e.Voltage(part,from,to),amps=conductance*volts;
                e.Pair(part,from,to,amps);
                heat+=volts*amps;
                O(name+".volts","V",volts);
                O(name+".amps","A",amps);
                O(name+".siemens","S",conductance);
                O(name+".heat","W",volts*amps);
            }
            Branch("driver.a-high","VDD","A",gOff+gOn*(1+u)*.5);
            Branch("driver.a-low","A","VSS",gOff+gOn*(1-u)*.5);
            Branch("driver.b-high","VDD","B",gOff+gOn*(1-u)*.5);
            Branch("driver.b-low","B","VSS",gOff+gOn*(1+u)*.5);
            Branch("receiver.high","VDD","RO",receive&&receiver?1/model.V("receiverHighOhms"):gOff);
            Branch("receiver.low","RO","VSS",receive&&!receiver?1/model.V("receiverLowOhms"):gOff);
            Branch("input.a","A","VSS",1/model.V("busInputOhms"));
            Branch("input.b","B","VSS",1/model.V("busInputOhms"));
            Branch("input.differential","A","B",1/model.V("differentialOhms"));
            foreach(string pin in new[] {"D","DE","REN"}) Branch("input."+pin,pin,"VSS",1/model.V("logicInputOhms"));
            Branch("supply.leakage","VDD","VSS",1/model.V("supplyLeakOhms"));
            double bias=live?model.V("idleAmps"):0,supply=e.Voltage(part,"VDD","VSS");
            e.Pair(part,"VDD","VSS",bias);
            heat+=supply*bias;
            void Capacitor(string name,string from,string to,double farads)
            {
                double volts=e.Voltage(part,from,to),old=layout.Pin(interval.Previous,part,from)-layout.Pin(interval.Previous,part,to);
                double amps=farads*(volts-old)/interval.Step;
                e.Pair(part,from,to,amps);
                stored+=.5*farads*volts*volts;
                oldStored+=.5*farads*old*old;
                defect+=.5*farads*(volts-old)*(volts-old);
                capacitorWork+=interval.Step*volts*amps;
                O(name+".charge","C",farads*volts);
                O(name+".displacement","A",amps);
            }
            foreach(string pin in DifferentialLinkModel.Pins.Where(p=>p!="VDD"&&p!="VSS")) Capacitor("pin."+pin,pin,"VSS",model.V("pinFarads"));
            Capacitor("bus.differential","A","B",model.V("busDifferentialFarads"));
            double ambient=part.Environment.At(interval.Midpoint),thermal=model.V("thermalCapacity")*(kelvin-oldKelvin);
            double ambientWork=interval.Step*model.V("ambientConductance")*(kelvin-ambient),target=DifferentialLinkHybrid.Target(interval.Memory,part.Id);
            e.Equation(part,DifferentialLinkModel.Drive,weight-oldWeight-interval.Step*model.WeightRate(target,weight));
            e.Equation(part,DifferentialLinkModel.Temperature,thermal+ambientWork-interval.Step*heat);
            O("weight","1",weight);
            O("target","1",target);
            O("driver-enabled","1",drive?1:0);
            O("receiver-enabled","1",receive?1:0);
            O("receiver-bit","1",receiver?1:0);
            O("temperature","K",kelvin);
            O("ambient","K",ambient);
            O("bias-current","A",bias);
            O("heat","W",heat);
            O("pin-energy","J",stored);
            O("pin-increment","J",stored-oldStored);
            O("pin-defect","J",defect);
            O("capacitor-work","J",capacitorWork);
            O("thermal-increment","J",thermal);
            O("ambient-work","J",ambientWork);
            O("thermal-closure","J",thermal+ambientWork-interval.Step*heat);
            O("differential","V",e.Voltage(part,"A","B"));
            O("common-mode","V",(e.Voltage(part,"A","VSS")+e.Voltage(part,"B","VSS"))*.5);
            if(e.Strict)
            {
                model.RequirePins(pin=>e.Voltage(part,pin,"VSS"));
                model.RequireKelvin(kelvin);
                model.RequireKelvin(ambient);
                InstrumentedInputs.Range(weight,-1,1,"Actual link finite conduction-weight state");
                foreach(string pin in DifferentialLinkModel.Pins)
                    if(Math.Abs(e.Currents[part.Id+":"+pin])>model.V("maximumPinAmps")) throw new InvalidOperationException("Actual transceiver conduction/displacement pin current exceeds declared support; no current clamp or damage protection is invented.");
                if(interval.Step>model.V("maximumStep")*(1+1e-10)) throw new InvalidOperationException("Accepted differential link interval exceeds explicit support.");
            }
        }
    }
}
