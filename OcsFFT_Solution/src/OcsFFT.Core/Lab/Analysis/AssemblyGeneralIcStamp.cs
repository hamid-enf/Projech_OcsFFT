using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyGeneralIcStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add,Func<string,double> initialPin)
        {
            var model=part.Analog?.GeneralIc;
            if(model==null) return;
            double supply=initialPin("VDD")-initialPin("VSS");
            InstrumentedInputs.Range(supply,0,model.V("maximumSupply"),"Initial actual general IC supply");
            foreach(string pin in model.Pins.Where(p=>p!="VSS"&&p!="VDD")) model.RequirePin(pin,initialPin(pin)-initialPin("VSS"),supply);
            model.RequireKelvin(part.Environment.Before);
            model.RequireKelvin(part.Environment.During);
            if(part.Environment.Timeline!=null) foreach(var edge in part.Environment.Timeline.Edges) model.RequireKelvin(edge.ValueAfter);
            // This row is an interval energy residual in joules, not a Kelvin error.
            // A 1e-8 J per-step allowance can accumulate beyond a 1e-7 J history budget.
            add(GeneralIcModel.Junction,"K",model.V("initialKelvin"),model.V("minimumKelvin"),model.V("maximumKelvin"),300,1e-12);
        }
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval interval)
        {
            var model=part.Analog.GeneralIc;
            double V(string pin) => e.Voltage(part,pin,"VSS");
            double supply=V("VDD"),kelvin=e.State(part,GeneralIcModel.Junction);
            double oldKelvin=layout.State(interval.Previous,part,GeneralIcModel.Junction);
            bool enabled=GeneralIcHybrid.Enabled(interval.Memory,part.Id)&&supply>=model.V("minimumSupply");
            int word=GeneralIcHybrid.DrivenWord(interval.Memory,part.Id);
            double heat=0,stored=0,priorStored=0,defect=0,capacitorWork=0;
            double idle=enabled?model.V("idleAmps"):0;
            e.Pair(part,"VDD","VSS",idle);
            heat+=supply*idle;
            void O(string key,string unit,double value) => e.Observe(part,"general-ic."+key,unit,value);
            void Resistance(string a,string b,double ohms,string name)
            {
                double voltage=e.Voltage(part,a,b),current=voltage/ohms;
                e.Pair(part,a,b,current);
                double watts=voltage*current;
                heat+=watts;
                O(name+".current","A",current);
                O(name+".heat","W",watts);
                O(name+".resistance","ohm",ohms);
            }
            foreach(string pin in model.DigitalInputs.Concat(model.AnalogPins))
                if(pin!="DISCH"&&pin!="CTRL") Resistance(pin,"VSS",model.V("inputOhms"),"input."+pin);
            foreach(string pin in model.OutputPins)
            {
                bool high=GeneralIcHybrid.OutputHigh(model,pin,word);
                bool active=enabled&&GeneralIcHybrid.OutputEnabled(model,pin,word);
                if(model.Function==GeneralIcFunction.OpenDrainComparator)
                {
                    Resistance(pin,"VSS",active&&!high?model.V("outputLowOhms"):model.V("offOhms"),"output."+pin+".sink");
                }
                else
                {
                    Resistance("VDD",pin,active&&high?model.V("outputHighOhms"):model.V("offOhms"),"output."+pin+".source");
                    Resistance(pin,"VSS",active&&!high?model.V("outputLowOhms"):model.V("offOhms"),"output."+pin+".sink");
                }
                O("output."+pin+".requested-high","1",high?1:0);
                O("output."+pin+".enabled","1",active?1:0);
            }
            if(model.Function==GeneralIcFunction.TimerLatch)
            {
                Resistance("VDD","CTRL",model.V("controlTopOhms"),"timer.control-top");
                Resistance("CTRL","VSS",model.V("controlBottomOhms"),"timer.control-bottom");
                Resistance("DISCH","VSS",enabled&&(word&1)==0?model.V("dischargeOhms"):model.V("offOhms"),"timer.discharge");
                O("timer.trigger-reference","V",V("CTRL")*.5);
                O("timer.threshold-reference","V",V("CTRL"));
            }
            if(model.IsAnalog)
            {
                double resistance=model.SwitchResistance(kelvin);
                if(model.Function==GeneralIcFunction.BilateralSwitch)
                    Resistance("A","B",enabled&&(word&1)!=0?resistance:model.V("offOhms"),"channel.A-B");
                else
                    for(int channel=0;channel<4;channel++)
                        Resistance("COM","X"+channel,enabled&&(word&4)!=0&&(word&3)==channel?resistance:model.V("offOhms"),"channel.COM-X"+channel);
            }
            PeripheralIcOutputs.DacBranches(model,word,enabled,Resistance);
            PowerTransferBranches.Stamp(model,word,enabled,kelvin,V,Resistance);
            int ambiguities=0;
            foreach(string pin in model.DigitalInputs)
            {
                bool previous=interval.Memory.Get(GeneralIcHybrid.Key(part.Id,"input."+pin))!=0;
                bool logic=GeneralIcHybrid.Logic(V(pin),supply,model.V("inputLowFraction"),model.V("inputHighFraction"),previous,out bool ambiguous);
                if(ambiguous) ambiguities++;
                O("input."+pin+".sampled","1",logic?1:0);
                O("input."+pin+".gray-band","1",ambiguous?1:0);
            }
            double capacitance=model.V("pinCapacitance");
            foreach(string pin in model.Pins.Where(p=>p!="VDD"&&p!="VSS"))
            {
                double v=V(pin),old=layout.Pin(interval.Previous,part,pin)-layout.Pin(interval.Previous,part,"VSS");
                double current=capacitance*(v-old)/interval.Step;
                e.Pair(part,pin,"VSS",current);
                stored+=.5*capacitance*v*v;
                priorStored+=.5*capacitance*old*old;
                defect+=.5*capacitance*(v-old)*(v-old);
                capacitorWork+=interval.Step*v*current;
                O("pin."+pin+".displacement","A",current);
                O("pin."+pin+".voltage","V",v);
            }
            double ambient=part.Environment.At(interval.Midpoint);
            model.RequireKelvin(ambient);
            double thermal=model.V("thermalCapacity")*(kelvin-oldKelvin);
            double ambientWork=interval.Step*model.V("ambientConductance")*(kelvin-ambient);
            e.Equation(part,GeneralIcModel.Junction,thermal+ambientWork-interval.Step*heat);
            O("supply","V",supply);
            O("junction","K",kelvin);
            O("ambient","K",ambient);
            O("idle-current","A",idle);
            O("heat","W",heat);
            O("pin-capacitor-stored","J",stored);
            O("pin-capacitor-previous","J",priorStored);
            O("pin-capacitor-defect","J",defect);
            O("pin-capacitor-work","J",capacitorWork);
            O("thermal-increment","J",thermal);
            O("ambient-work","J",ambientWork);
            O("thermal-closure","J",interval.Step*heat-thermal-ambientWork);
            O("interval-enabled","1",enabled?1:0);
            O("interval-driven-word","1",word);
            O("input-gray-count","1",ambiguities);
            if(e.Strict)
            {
                InstrumentedInputs.Range(supply,0,model.V("maximumSupply"),"Actual general IC supply");
                model.RequireKelvin(kelvin);
                foreach(string pin in model.Pins.Where(p=>p!="VSS"&&p!="VDD")) model.RequirePin(pin,V(pin),supply);
                foreach(string pin in model.Pins)
                    if(Math.Abs(e.Currents[part.Id+":"+pin])>model.V("maximumPinAmps")) throw new InvalidOperationException("Actual general IC pin conduction/displacement current exceeds retained support; no ESD protection, clamp or damage law is invented.");
                if(enabled&&model.Function==GeneralIcFunction.OpenDrainComparator)
                    foreach(string pin in new[] {"INP","INN"}) InstrumentedInputs.Range(V(pin),model.V("commonModeLow"),supply-model.V("commonModeHigh"),"Actual comparator common-mode support");
            }
        }
    }
}
