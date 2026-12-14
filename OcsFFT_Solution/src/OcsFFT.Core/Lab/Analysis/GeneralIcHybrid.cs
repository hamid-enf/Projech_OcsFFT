using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class GeneralIcHybrid
    {
        public static string Key(string component,string name) => component+".general-ic."+name;
        private static double Get(IReadOnlyDictionary<string,double> state,string component,string name)
            => state.TryGetValue(Key(component,name),out double value)?value:0;
        private static bool Bit(double word,int bit) => (((int)word>>bit)&1)!=0;
        public static int DrivenWord(AssemblyMemory memory,string id) => (int)memory.Get(Key(id,"driven"));
        public static bool Enabled(AssemblyMemory memory,string id) => memory.Get(Key(id,"powered"))!=0&&memory.Get(Key(id,"shutdown"))==0;
        public static bool Logic(double volts,double supply,double low,double high,bool previous,out bool ambiguous)
        {
            ambiguous=false;
            if(supply<=0) return false;
            if(volts<=low*supply) return false;
            if(volts>=high*supply) return true;
            ambiguous=true;
            return previous;
        }
        public static void Initialize(GeneralIcModel model,string id,Func<string,double> relativePin,Dictionary<string,double> target)
        {
            double supply=relativePin("VDD");
            if(supply<0||supply>model.V("maximumSupply")) throw new ArgumentException("Initial general IC rails exceed explicit actual supply support.");
            bool powered=supply>=model.V("minimumSupply");
            target[Key(id,"powered")]=powered?1:0;
            target[Key(id,"shutdown")]=model.V("initialKelvin")>=model.V("shutdownKelvin")?1:0;
            target[Key(id,"driven")]=powered?model.V("initialOutputWord"):0;
            target[Key(id,"requested")]=powered?model.V("initialOutputWord"):0;
            target[Key(id,"latch")]=powered?model.V("initialOutputWord"):0;
            target[Key(id,"shift")]=powered?model.V("initialShiftWord"):0;
            target[Key(id,"pending")]=0;
            target[Key(id,"pending-word")]=0;
            target[Key(id,"due")]=0;
            target[Key(id,"last-clock")]= -1;
            target[Key(id,"last-data")]=0;
            target[Key(id,"hold-until")]=0;
            target[Key(id,"decisions")]=0;
            target[Key(id,"events")]=0;
            target[Key(id,"ambiguous-count")]=0;
            PeripheralIcHybrid.Initialize(model,id,target);
            foreach(string pin in model.DigitalInputs)
            {
                bool value=Logic(relativePin(pin),supply,model.V("inputLowFraction"),model.V("inputHighFraction"),false,out _);
                target[Key(id,"input."+pin)]=value?1:0;
            }
        }
        public static double? NextEvent(AssemblyMemory memory,string id,double time)
        {
            double? peripheral=PeripheralIcHybrid.NextEvent(memory,id,time);
            if(memory.Get(Key(id,"pending"))==0) return peripheral;
            double due=memory.Get(Key(id,"due"));
            if(due<=time) return peripheral;
            return peripheral.HasValue?Math.Min(due,peripheral.Value):due;
        }
        public static void Commit(GeneralIcModel model,string id,double seconds,Func<string,double> relativePin,double kelvin,Dictionary<string,double> next)
        {
            double Read(string key) => Get(next,id,key);
            void Write(string key,double value) => next[Key(id,key)]=value;
            double supply=relativePin("VDD");
            bool wasPowered=Read("powered")!=0;
            bool powered=supply>=model.V("minimumSupply");
            bool off=Read("shutdown")!=0?kelvin>model.V("restartKelvin"):kelvin>=model.V("shutdownKelvin");
            Write("powered",powered?1:0);
            Write("shutdown",off?1:0);
            if(!powered||off)
            {
                Write("driven",0);
                Write("requested",0);
                Write("latch",0);
                Write("shift",0);
                Write("pending",0);
                Write("hold-until",0);
                PeripheralIcHybrid.Disable(model,id,next);
                foreach(string pin in model.DigitalInputs)
                {
                    bool input=Logic(relativePin(pin),supply,model.V("inputLowFraction"),model.V("inputHighFraction"),Read("input."+pin)!=0,out _);
                    Write("input."+pin,input?1:0);
                }
                return;
            }
            if(!wasPowered)
            {
                Write("latch",model.V("initialOutputWord"));
                Write("shift",model.V("initialShiftWord"));
                Write("last-data",seconds);
                Write("last-clock",-1);
            }
            if(Read("pending")!=0&&Read("due")<=seconds)
            {
                Write("driven",Read("pending-word"));
                Write("pending",0);
                Write("events",Read("events")+1);
            }
            var before=new Dictionary<string,bool>(StringComparer.Ordinal);
            var inputs=new Dictionary<string,bool>(StringComparer.Ordinal);
            int ambiguous=0;
            foreach(string pin in model.DigitalInputs)
            {
                before[pin]=Read("input."+pin)!=0;
                inputs[pin]=Logic(relativePin(pin),supply,model.V("inputLowFraction"),model.V("inputHighFraction"),before[pin],out bool gray);
                if(gray) ambiguous++;
                Write("input."+pin,inputs[pin]?1:0);
            }
            Write("ambiguous-count",ambiguous);
            bool I(string pin) => inputs[pin];
            bool Rising(string pin) => !before[pin]&&inputs[pin];
            string dataPin=model.Function==GeneralIcFunction.DFlipFlop?"D":model.Function==GeneralIcFunction.ShiftRegister8?"SER":null;
            if(dataPin!=null)
            {
                bool asyncActive=model.Function==GeneralIcFunction.DFlipFlop?!I("RESETN")||!I("SETN"):!I("CLEARN");
                if(asyncActive) Write("hold-until",0);
                if(before[dataPin]!=I(dataPin))
                {
                    if(!asyncActive&&seconds<Read("hold-until")) throw new InvalidOperationException("Represented data hold support violated; no deterministic metastability resolution is invented.");
                    Write("last-data",seconds);
                }
            }
            int latch=(int)Read("latch"),shift=(int)Read("shift");
            int requested=latch;
            if(PeripheralIcDefinition.IsPeripheral(model.Function))
            {
                requested=PeripheralIcHybrid.Commit(model,id,seconds,relativePin,before,inputs,next);
                latch=(int)Read("latch");
                shift=(int)Read("shift");
            }
            else switch(model.Function)
            {
                case GeneralIcFunction.TimerLatch:
                    double control=relativePin("CTRL"),trigger=relativePin("TRIG"),threshold=relativePin("THRESH");
                    if(relativePin("RESET")<=supply*model.V("resetFraction")) latch=0;
                    else if(threshold>=control) latch=0;
                    else if(trigger<control*.5) latch=1;
                    requested=latch;
                    break;
                case GeneralIcFunction.OpenDrainComparator:
                    double difference=relativePin("INP")-relativePin("INN")-model.V("comparatorOffset");
                    double half=model.V("comparatorHysteresis")*.5;
                    if(latch==0&&difference>half) latch=1;
                    else if(latch!=0&&difference< -half) latch=0;
                    requested=latch;
                    break;
                case GeneralIcFunction.DFlipFlop:
                    bool reset=!I("RESETN"),set=!I("SETN");
                    if(reset&&set) throw new InvalidOperationException("Simultaneous asynchronous SET/RESET is unsupported; no fabricated valid complementary state is substituted.");
                    if(reset) latch=0;
                    else if(set) latch=1;
                    else
                    {
                        CheckClock("CLK");
                        if(Rising("CLK")) latch=I("D")?1:0;
                    }
                    requested=latch;
                    break;
                case GeneralIcFunction.ShiftRegister8:
                    bool shiftEdge=Rising("SCLK"),latchEdge=Rising("RCLK");
                    if(shiftEdge&&latchEdge) throw new InvalidOperationException("Coincident sampled shift/storage clocks are refused because their physical ordering is unresolved.");
                    if(!I("CLEARN")) shift=0;
                    else
                    {
                        CheckClock("SCLK");
                        if(shiftEdge) shift=((shift<<1)|(I("SER")?1:0))&255;
                    }
                    if(latchEdge) latch=shift;
                    requested=latch|((shift>>7)&1)<<8|(I("OEN")?512:0);
                    break;
                case GeneralIcFunction.BilateralSwitch:
                    requested=I("EN")?1:0;
                    break;
                case GeneralIcFunction.AnalogMux4:
                    requested=(I("A0")?1:0)|(I("A1")?2:0)|(I("EN")?4:0);
                    break;
                default:
                    latch=model.Gate(I("A"),model.Function==GeneralIcFunction.SchmittInverter?false:I("B"))?1:0;
                    requested=latch;
                    break;
            }
            Write("latch",latch);
            Write("shift",shift);
            Write("decisions",Read("decisions")+1);
            if(requested==(int)Read("requested")) return;
            Write("requested",requested);
            if(requested==(int)Read("driven"))
            {
                Write("pending",0);
                return;
            }
            int priorWord=(int)Read("driven");
            bool risingBits=(requested&~priorWord)!=0,fallingBits=(priorWord&~requested)!=0;
            double delay=Math.Max(risingBits?model.V("delayRise"):0,fallingBits?model.V("delayFall"):0);
            Write("pending",1);
            Write("pending-word",requested);
            Write("due",seconds+delay);
            void CheckClock(string clock)
            {
                if(!Rising(clock)) return;
                if(seconds-Read("last-data")<model.V("setupTime")) throw new InvalidOperationException("Represented setup support violated, including unresolved same-endpoint data/clock ordering.");
                if(Read("last-clock")>=0&&seconds-Read("last-clock")<model.V("minimumClockPeriod")) throw new InvalidOperationException("Actual represented active clock separation exceeds retained frequency support.");
                Write("last-clock",seconds);
                Write("hold-until",seconds+model.V("holdTime"));
            }
        }
        public static IReadOnlyDictionary<string,double> Owned(AssemblyMemory memory,string id)
        {
            string prefix=Key(id,"");
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(memory.Copy().Where(p=>p.Key.StartsWith(prefix,StringComparison.Ordinal)).ToDictionary(p=>p.Key.Substring(prefix.Length),p=>p.Value,StringComparer.Ordinal));
        }
        public static bool OutputHigh(GeneralIcModel model,string pin,int word)
        {
            if(PeripheralIcDefinition.IsPeripheral(model.Function)) return PeripheralIcOutputs.High(model,pin,word);
            if(model.Function==GeneralIcFunction.DFlipFlop) return pin=="Q"?Bit(word,0):!Bit(word,0);
            if(model.Function==GeneralIcFunction.ShiftRegister8) return pin=="SEROUT"?Bit(word,8):Bit(word,int.Parse(pin.Substring(1),System.Globalization.CultureInfo.InvariantCulture));
            return Bit(word,0);
        }
        public static bool OutputEnabled(GeneralIcModel model,string pin,int word)
            => PeripheralIcDefinition.IsPeripheral(model.Function)?PeripheralIcOutputs.Enabled(model,pin,word):model.Function!=GeneralIcFunction.ShiftRegister8||pin=="SEROUT"||!Bit(word,9);
    }
}
