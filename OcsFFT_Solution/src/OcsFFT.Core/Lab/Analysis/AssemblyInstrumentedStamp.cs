using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyInstrumentedStamp
    {
        public static void Apply(AssemblyEvaluation x,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval interval)
        {
            var e=part.Instrumented;
            var p=e.Model;
            double dt=interval.Step;
            double Old(string key) => layout.State(interval.Previous,part,key);
            double OldVoltage(string a,string b) => layout.Pin(interval.Previous,part,a)-layout.Pin(interval.Previous,part,b);
            double ambient=part.Environment.At(interval.Midpoint);
            if(e.Temperature!=null)
            {
                var m=e.Temperature;
                double t=x.State(part,"temperature"),v=x.Voltage(part,"1","2"),r=m.Resistance(t),i=v/r;
                InstrumentedInputs.Range(ambient,p["minimumKelvin"],p["maximumKelvin"],"Sensor ambient");
                if(x.Strict&&(Math.Abs(v)>p["maximumVolts"]||v*i>p["maximumWatts"])) throw new InvalidOperationException("Wired sensor exceeds electrical support.");
                x.Pair(part,"1","2",i);
                x.Equation(part,"temperature",p["heatCapacity"]*(t-Old("temperature"))/dt+p["thermalConductance"]*(t-ambient)-v*i);
                x.Observe(part,"temperature","K",t);
                x.Observe(part,"resistance","ohm",r);
                x.Observe(part,"joule","W",v*i);
            }
            else if(e.Photodiode!=null)
            {
                double v=x.Voltage(part,"A","K"),photo=x.State(part,"photocurrent"),watts=part.Drive.At(interval.Midpoint);
                double j=e.Photodiode.TrialCurrent(v,photo),ic=p["junctionC"]*(v-OldVoltage("A","K"))/dt;
                if(x.Strict) e.Photodiode.ConductiveCurrent(v,photo);
                x.Pair(part,"A","K",j+ic);
                x.Equation(part,"photocurrent",(photo-Old("photocurrent"))/dt-(e.Photodiode.PhotoTarget(watts)-photo)/p["collectionTau"]);
                x.Observe(part,"incident","W",watts);
                x.Observe(part,"photocurrent","A",photo);
                x.Observe(part,"junction","V",v);
                x.Observe(part,"stored","J",.5*p["junctionC"]*v*v);
                x.Observe(part,"method-defect","J",.5*p["junctionC"]*Math.Pow(v-OldVoltage("A","K"),2));
            }
            else if(e.Hall!=null)
            {
                double supply=x.Voltage(part,"VCC","GND"),output=x.Voltage(part,"OUT","GND"),source=x.State(part,"internal-source");
                double field=part.Drive.At(interval.Midpoint),i=e.Hall.OutputCurrent(source,output);
                if(x.Strict) InstrumentedInputs.Range(output,0,supply,"Wired Hall output support");
                x.Equation(part,"internal-source",(source-Old("internal-source"))-dt*(e.Hall.Target(field,supply)-source)/p["responseTau"]);
                StageCurrent(x,part,"OUT","VCC","GND",i);
                x.Pair(part,"VCC","GND",p["supplyAmps"]);
                x.Observe(part,"field","T",field);
                x.Observe(part,"internal-source","V",source);
                x.Observe(part,"output","V",output);
                x.Observe(part,"output-current","A",i);
            }
            else if(e.Connector!=null)
            {
                double depth=part.Drive.At(interval.Midpoint);
                bool engaged=interval.Memory.Get(part.Id+".engaged")!=0;
                foreach(var path in e.Connector.Paths)
                {
                    int index=System.Linq.Enumerable.ToList(e.Connector.Paths).IndexOf(path);
                    string key=path.Id+".temperature";
                    double t=x.State(part,key),v=x.Voltage(part,path.Id+".A",path.Id+".B");
                    double r=e.Connector.Resistance(index,t,depth,engaged),i=v/r;
                    InstrumentedInputs.Range(ambient,p["minimumKelvin"],p["maximumKelvin"],"Connector ambient");
                    if(x.Strict&&Math.Abs(i)>p["maximumAmps"]) throw new InvalidOperationException("Wired connector per-path current exceeds support.");
                    x.Pair(part,path.Id+".A",path.Id+".B",i);
                    x.Equation(part,key,path.ThermalCapacity*(t-Old(key))/dt+path.AmbientConductance*(t-ambient)-v*i);
                    x.Observe(part,key,"K",t);
                    x.Observe(part,path.Id+".resistance","ohm",r);
                    x.Observe(part,path.Id+".joule","W",v*i);
                }
                x.Observe(part,"depth","m",depth);
                x.Observe(part,"engaged","1",engaged?1:0);
            }
            else if(e.Regulator!=null)
            {
                double input=x.Voltage(part,"IN","GND"),output=x.Voltage(part,"OUT","GND"),t=x.State(part,"junction");
                bool off=interval.Memory.Get(part.Id+".shutdown")!=0;
                double pass=e.Regulator.PassCurrent(input,output,off),heat=e.Regulator.PassHeat(input,output,pass);
                InstrumentedInputs.Range(ambient,p["minimumKelvin"],p["maximumKelvin"],"Regulator ambient");
                x.Pair(part,"IN","OUT",pass);
                x.Pair(part,"IN","GND",p["idleAmps"]);
                x.Pair(part,"OUT","GND",output/p["offOhms"]);
                x.Equation(part,"junction",p["heatCapacity"]*(t-Old("junction"))/dt+(t-ambient)/p["thermalResistance"]-heat);
                x.Observe(part,"junction","K",t);
                x.Observe(part,"output","V",output);
                x.Observe(part,"pass-current","A",pass);
                x.Observe(part,"device-heat","W",heat);
                x.Observe(part,"interval-shutdown","1",off?1:0);
            }
            else if(e.Buck!=null) Buck(x,layout,part,interval);
            else Amplifier(x,layout,part,interval);
        }
        private static void StageCurrent(AssemblyEvaluation x,AssemblyComponent part,string output,string positive,string negative,double outward)
        {
            if(outward>=0) x.Pair(part,positive,output,outward);
            else x.Pair(part,output,negative,-outward);
        }
        private static void Amplifier(AssemblyEvaluation x,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval interval)
        {
            var m=part.Instrumented.Amplifier;
            var p=m.Inputs;
            double negative=x.Pin(part,"V-"),positive=x.Pin(part,"V+"),span=positive-negative;
            double plus=x.Pin(part,"IN+")-negative,minus=x.Pin(part,"IN-")-negative;
            double center=span*.5;
            m.RequireInputs(plus-center,minus-center,-center,center);
            bool instrumentation=m.Family==InstrumentedFamily.InstrumentationAmplifier;
            double reference=instrumentation?x.Pin(part,"REF")-negative:0;
            if(x.Strict&&instrumentation) InstrumentedInputs.Range(reference,0,span,"Wired instrumentation REF support");
            double target;
            if(instrumentation)
            {
                double rg1=x.State(part,"rg1-current"),rg2=x.State(part,"rg2-current");
                double common=(plus+minus)*.5-center-p["signalReference"];
                double inputError=p["offsetVolts"]+common/Math.Pow(10,p["cmrrDb"]/20);
                x.Equation(part,"rg1-current",x.Voltage(part,"RG1","IN+")-inputError*.5);
                x.Equation(part,"rg2-current",x.Voltage(part,"RG2","IN-")+inputError*.5);
                StageCurrent(x,part,"RG1","V+","V-",-rg1);
                StageCurrent(x,part,"RG2","V+","V-",-rg2);
                double differential=p["gainBase"]*(plus-minus+inputError)-p["gainOhms"]*(rg1-rg2)*.5;
                target=Math.Clamp(reference+differential,p["outputHeadroom"],span-p["outputHeadroom"]);
                x.Pair(part,"REF","V-",reference/p["referenceOhms"]);
            }
            else target=center+m.Target(plus-center,minus-center,0,-center,center);
            double first=x.State(part,"first-state"),second=x.State(part,"second-state");
            double oldFirst=layout.State(interval.Previous,part,"first-state"),oldSecond=layout.State(interval.Previous,part,"second-state");
            x.Equation(part,"first-state",first-FirstPole(m,oldFirst,target,interval.Step));
            x.Equation(part,"second-state",second-SecondPole(m,oldSecond,first,interval.Step));
            double output=x.Pin(part,"OUT")-negative,current=m.OutputCurrent(second,output);
            if(x.Strict) InstrumentedInputs.Range(output,0,span,"Wired amplifier output support");
            StageCurrent(x,part,"OUT","V+","V-",current);
            x.Pair(part,"IN+","V-",m.InputCurrent(plus-center));
            x.Pair(part,"IN-","V-",m.InputCurrent(minus-center));
            x.Pair(part,"V+","V-",p["idleAmps"]);
            x.Observe(part,"output","V",output);
            x.Observe(part,"output-current","A",current);
            x.Observe(part,"target","V",target);
            x.Observe(part,"first-state","V",first);
            x.Observe(part,"second-state","V",second);
        }
        private static double FirstPole(PrecisionAmplifierConstruction model,double previous,double target,double actualInterval)
        {
            if(!double.IsFinite(actualInterval)||actualInterval<=0) throw new ArgumentException("Representable positive actual integration interval required.");
            double ratio=actualInterval/model.FirstTau;
            double implicitState=(previous+ratio*target)/(1+ratio);
            double increment=Math.Clamp(implicitState-previous,-model.Inputs["slewRate"]*actualInterval,model.Inputs["slewRate"]*actualInterval);
            return previous+increment;
        }
        private static double SecondPole(PrecisionAmplifierConstruction model,double previous,double first,double actualInterval)
        {
            if(!double.IsFinite(actualInterval)||actualInterval<=0) throw new ArgumentException("Representable positive actual integration interval required.");
            if(model.SecondTau==0) return first;
            double ratio=actualInterval/model.SecondTau;
            return (previous+ratio*first)/(1+ratio);
        }
        private static void Buck(AssemblyEvaluation x,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval interval)
        {
            var m=part.Instrumented.Buck;
            var p=m.Inputs;
            double input=x.Voltage(part,"VIN","GND"),output=x.Voltage(part,"VOUT","GND");
            InstrumentedInputs.Range(input,p["minimumInputV"],p["maximumInputV"],"Wired buck supply");
            double current=x.State(part,"inductor-current"),t=x.State(part,"construction-temperature");
            bool high=interval.Memory.Get(part.Id+".high")!=0;
            double r=m.PathResistance(high),power=current*current*r,ambient=part.Environment.At(interval.Midpoint);
            InstrumentedInputs.Range(ambient,p["minimumKelvin"],p["maximumKelvin"],"Wired buck ambient support");
            double previousCurrent=layout.State(interval.Previous,part,"inductor-current");
            double previousOutput=layout.Pin(interval.Previous,part,"VOUT")-layout.Pin(interval.Previous,part,"GND");
            x.Pair(part,high?"VIN":"GND","VOUT",current);
            x.Pair(part,"VOUT","GND",p["outputC"]*(output-previousOutput)/interval.Step);
            x.Equation(part,"inductor-current",p["inductance"]*(current-previousCurrent)/interval.Step+current*r+output-(high?input:0));
            x.Equation(part,"construction-temperature",p["heatCapacity"]*(t-layout.State(interval.Previous,part,"construction-temperature"))/interval.Step+(t-ambient)/p["thermalResistance"]-power);
            if(x.Strict) m.RequireState(current,output,t);
            x.Observe(part,"high-phase","1",high?1:0);
            x.Observe(part,"duty","1",interval.Memory.Get(part.Id+".duty"));
            x.Observe(part,"inductor-current","A",current);
            x.Observe(part,"construction-temperature","K",t);
            x.Observe(part,"construction-heat","W",power);
            x.Observe(part,"stored","J",m.MagneticEnergy(current)+m.CapacitorEnergy(output));
            x.Observe(part,"method-defect","J",.5*p["inductance"]*Math.Pow(current-previousCurrent,2)+.5*p["outputC"]*Math.Pow(output-previousOutput,2));
        }
    }
}
